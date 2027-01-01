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
    /// -HATCH, the command-line HATCH: points picked or objects selected, its Properties, Advanced options and draw order
    /// typed, in the words of AutoCAD 2021's.
    /// </summary>
    internal static partial class CadCommands
    {
        internal const string HatchIslandsKey = "hatch.islands";
        internal const string HatchRetainKey = "hatch.retain";
        internal const string HatchSeparateKey = "hatch.separate";
        internal const string HatchOrderKey = "hatch.order";
        internal const string HatchInheritKey = "hatch.inherit";

        /// <summary>The words of the point prompt of HATCH ("Pick internal point"), which the Hatch Creation tab looks for to know HATCH is back from one of its options.</summary>
        internal static readonly string HatchPointMessage = CadTexts.Get("cmd.hatch-typed.pick-internal-point");

        /// <summary>The key HPDLGMODE is kept under: 0 the command line alone, 1 the Hatch dialog, 2 the Hatch Creation tab as AutoCAD starts.</summary>
        internal const string HatchDialogModeKey = "hpdlgmode";

        /// <summary>The draw orders -HATCH offers, as AutoCAD writes them; the fourth, behind the boundary, is its start.</summary>
        private static readonly string[] HatchOrders =
        {
            "do Not assign", // not translated: keywords
            "send to Back", // not translated: keywords
            "bring to Front", // not translated: keywords
            "send beHind boundary", // not translated: keywords
            "bring in front of bounDary", // not translated: keywords
        };

        /// <summary>
        /// -HATCH: "Current hatch pattern:  ANSI31", then "Specify internal point or [Properties/Select objects/draW
        /// boundary/remove Boundaries/Advanced/DRaw order/Origin/ANnotative/hatch COlor/LAyer/Transparency]:" until Enter, each
        /// point finding the area round it with its islands (Undo takes the last back; a point in an area already specified
        /// says so), Select objects taking closed objects, Properties asking the pattern typed
        /// (<see cref="HatchPropertiesTyped"/>), draW boundary a shape drawn point by point (<see cref="HatchDrawBoundary"/>),
        /// remove Boundaries taking loops out (<see cref="HatchRemoveBoundaries"/>), Advanced options Boundary set, Retain
        /// boundary, Island detection, Style, Associativity, Gap tolerance and separate Hatches, DRaw order where the hatch goes
        /// in the draw order (behind its boundary as AutoCAD starts), Origin, hatch COlor, LAyer and Transparency (kept in the
        /// document's <see cref="CadHatchSettings"/>, as AutoCAD keeps HPCOLOR and the rest), and ANnotative, which makes each
        /// hatch annotative at the annotation scale of its space. Enter makes the hatch, or a hatch of each area where they are to be separate, as one undo step. The
        /// settings are the document's, as HATCH's are.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchTyped(CadCommandContext c)
        {
            CadHatchSettings settings = c.Document.HatchSettings.Clone();
            var picks = new List<IReadOnlyList<CadBoundaryLoop>>();
            // The area the objects selected make, which the next selection takes the place of.
            IReadOnlyList<CadBoundaryLoop> selected = null;
            var run = new HatchRun();

            while (true)
            {
                c.Write(CadTexts.Format("cmd.hatch-typed.current-hatch-pattern", HatchPatternShown(settings)));
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.hatch-typed.specify-internal-point"),
                        null,
                        new[]
                        {
                            "Properties",
                            "Select objects",
                            "draW boundary",
                            "remove Boundaries",
                            "Advanced",
                            "DRaw order",
                            "Origin",
                            "ANnotative",
                            "hatch COlor",
                            "LAyer",
                            "Transparency",
                        }
                    )
                    .Hiding("Undo");

                // The settings are the live ones: HPSCALE, HPNAME and the rest changed with a transparent 'HPSCALE while the
                // prompt waited are the ones the hatch is made with, as in AutoCAD. Every keyword below writes its changes back
                // to the document at once, so nothing of this run's is lost.
                settings = c.Document.HatchSettings.Clone();

                if (c.Input.IsPoint)
                {
                    GeoPoint2 inside = c.Input.Point;
                    IReadOnlyList<CadBoundaryLoop> Looked(IReadOnlyCollection<string> among)
                    {
                        using (c.LongWork(CadTexts.Get("cmd.hatch-typed.hatching")))
                        {
                            return CadBoundaryFinder.Find(
                                c.Document,
                                c.Space,
                                inside,
                                c.Session.Tolerance,
                                c.Session.WorkView?.VisibleBox,
                                among,
                                settings.GapTolerance,
                                GapPixel(c),
                                climb: ClimbAllowed(c.Session)
                            );
                        }
                    }

                    IReadOnlyList<CadBoundaryLoop> loops;

                    if (run.Candidates == null)
                    {
                        c.Write(CadTexts.Get("cmd.hatch-typed.selecting-everything-visible"));
                        c.Write(CadTexts.Get("cmd.hatch-typed.analyzing-the-selected-data"));
                        loops = Looked(null);

                        if (loops == null)
                        {
                            c.Write(CadTexts.Get("cmd.hatch-typed.valid-hatch-boundary-not-found"));
                        }
                    }
                    else
                    {
                        // A boundary set that holds no area round the point is said so, as AutoCAD 2021's console says it, and the
                        // search goes on among every object: a point inside a square outside the set hatches the square all the
                        // same (probed: a set of one rectangle, a point in another, both words and the hatch of the second).
                        loops = Looked(run.Candidates);

                        if (loops == null)
                        {
                            c.Write(CadTexts.Get("cmd.hatch-typed.valid-hatch-boundary-not-found"));
                            loops = Looked(null);
                        }
                    }

                    if (loops != null)
                    {
                        c.Write(CadTexts.Get("cmd.hatch-typed.analyzing-internal-islands"));

                        if (Specified(picks, loops[0], c.Session.Tolerance))
                        {
                            c.Write(CadTexts.Get("cmd.hatch-typed.this-area-has-already-been-specified"));
                        }
                        else
                        {
                            picks.Add(
                                c.Remembered(HatchIslandsKey, 1.0) != 0.0
                                    ? loops
                                    : loops.Where(l => l.Depth == 0).ToList()
                            );
                        }
                    }
                }
                else if (c.Input.Is("Undo"))
                {
                    if (picks.Count > 0)
                    {
                        picks.RemoveAt(picks.Count - 1);
                    }
                    else
                    {
                        c.Write(CadTexts.Get("cmd.common.nothing-to-undo"));
                    }
                }
                else if (c.Input.Is("Properties"))
                {
                    foreach (CadPrompt prompt in HatchPropertiesTyped(c, settings, null, true))
                    {
                        yield return prompt;
                    }

                    c.Document.HatchSettings = settings.Clone();
                }
                else if (c.Input.Is("Select objects"))
                {
                    DropPickedTextIslands(picks);
                    yield return CadPrompt.ForSelection();
                    IReadOnlyList<CadBoundaryLoop> loops = LoopsOfSelected(c, out int passed);

                    if (passed > 0)
                    {
                        c.Write(
                            CadTexts.Plural(
                                "cmd.hatch-typed.objects-are-not-closed-and-cannot",
                                passed,
                                passed.ToString(CultureInfo.InvariantCulture)
                            )
                        );
                    }

                    // AutoCAD 2021 hatches what is selected last, with the points picked: a selection of a rectangle, then one
                    // of the text in it, hatches nothing and says so.
                    if (c.Input.Handles.Count > 0)
                    {
                        picks.Remove(selected);
                        selected = loops.Count > 0 ? loops : null;
                        run.Unfilled |= loops.Count == 0 && AnyWords(c);
                    }

                    if (loops.Count > 0)
                    {
                        picks.Add(loops);
                    }
                }
                else if (c.Input.Is("draW boundary"))
                {
                    foreach (CadPrompt prompt in HatchDrawBoundary(c, settings, run, picks))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("remove Boundaries"))
                {
                    foreach (CadPrompt prompt in HatchRemoveBoundaries(c, picks))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Advanced"))
                {
                    foreach (CadPrompt prompt in HatchAdvanced(c, settings, run))
                    {
                        yield return prompt;
                    }

                    c.Document.HatchSettings = settings.Clone();
                }
                else if (c.Input.Is("DRaw order"))
                {
                    int order = (int)c.Remembered(HatchOrderKey, 3.0);
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.hatch-typed.enter-draw-order"),
                        HatchOrders,
                        HatchOrders[order]
                    );
                    int chosen = Array.FindIndex(HatchOrders, o => c.Input.Is(o));

                    if (chosen >= 0)
                    {
                        c.Remember(HatchOrderKey, chosen);
                    }
                }
                else if (c.Input.Is("Origin"))
                {
                    foreach (CadPrompt prompt in HatchOrigin(c, settings, run))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("ANnotative"))
                {
                    foreach (CadPrompt prompt in HatchAnnotative(c, settings))
                    {
                        yield return prompt;
                    }

                    c.Document.HatchSettings = settings.Clone();
                }
                else if (c.Input.Is("hatch COlor"))
                {
                    foreach (CadPrompt prompt in HatchColors(c, settings))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("LAyer"))
                {
                    foreach (CadPrompt prompt in HatchLayer(c, settings))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Transparency"))
                {
                    foreach (CadPrompt prompt in HatchTransparency(c, settings))
                    {
                        yield return prompt;
                    }
                }
                else
                {
                    break;
                }
            }

            if (picks.Count > 0)
            {
                MakeHatches(
                    c,
                    picks,
                    settings,
                    c.Remembered(HatchSeparateKey, 0.0) != 0.0,
                    c.Remembered(HatchRetainKey, 0.0) != 0.0,
                    (int)c.Remembered(HatchOrderKey, 3.0),
                    run
                );
            }
            else
            {
                if (run.Unfilled)
                {
                    // AutoCAD 2021 says so when the shapes drawn closed no area; a gradient is a fill too.
                    c.Write(
                        UnableToFill(settings.Type == CadHatchType.Solid || settings.Type == CadHatchType.Gradient)
                    );
                }

                KeepStrayPolylines(c, run);
            }
        }

        // Whether a selection took a text, an MTEXT or an attribute definition.
        private static bool AnyWords(CadCommandContext c) =>
            c.Input.Handles.Any(h => c.Document.FindEntity(h) is DxfDBText or DxfMText);

        private static string UnableToFill(bool fill) =>
            fill
                ? CadTexts.Get("cmd.hatch-typed.unable-to-fill-the-boundary-with")
                : CadTexts.Get("cmd.hatch-typed.unable-to-hatch-the-boundary");

        /// <summary>
        /// The colours of a gradient asked as "Single color" and "Two color" ask them: "New gradient color
        /// [Truecolor/COlorbook] &lt;5 (blue)&gt;:" and, for two colours, "New gradient second color:[Truecolor/COlorbook]
        /// &lt;2 (yellow)&gt;:", or, for one, "Specify a shade or tint value (0-1) &lt;1.0000&gt;:". Each colour is a name from
        /// red to white, an index 1 to 255, Truecolor and its "Red,Green,Blue:", or red, green and blue as 255,128,0; a colour
        /// that is none is said so and asked again, and one of a gradient is of its own, not ByLayer or ByBlock. A tint outside 0
        /// to 1 is taken as the nearer end.
        /// </summary>
        private static IEnumerable<CadPrompt> GradientColorsTyped(
            CadCommandContext c,
            CadHatchSettings settings,
            bool one
        )
        {
            foreach (
                CadPrompt prompt in ColorAsked(
                    c,
                    CadTexts.Prompt("cmd.hatch-typed.new-gradient-color", "[Truecolor/COlorbook]", null),
                    HatchColorOffered(settings.GradientColor1),
                    false,
                    false,
                    color => settings.GradientColor1 = color
                )
            )
            {
                yield return prompt;
            }

            if (!one)
            {
                foreach (
                    CadPrompt prompt in ColorAsked(
                        c,
                        CadTexts.Prompt("cmd.hatch-typed.new-gradient-second-color", "[Truecolor/COlorbook]", null),
                        HatchColorOffered(settings.GradientColor2),
                        false,
                        false,
                        color => settings.GradientColor2 = color
                    )
                )
                {
                    yield return prompt;
                }

                yield break;
            }

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.hatch-typed.specify-a-shade-or-tint-value"),
                    settings.GradientTint.ToString("0.0000", CultureInfo.InvariantCulture)
                );

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                if (
                    double.TryParse(
                        c.Input.Text.Trim(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double tint
                    )
                    && !double.IsNaN(tint)
                    && !double.IsInfinity(tint)
                )
                {
                    settings.GradientTint = Math.Max(0.0, Math.Min(1.0, tint));
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.common.requires-numeric-value"));
            }
        }

        /// <summary>The name "Current hatch pattern" gives: SOLID/_SOLID, _USER/_U, or the pattern's (kept unchanged after Gradient, as AutoCAD 2021 prints it).</summary>
        private static string HatchPatternShown(CadHatchSettings settings) =>
            settings.PatternType == CadHatchType.Solid ? settings.SolidPatternName
            : settings.PatternType == CadHatchType.UserDefined ? settings.UserPatternName
            : settings.PatternName;

        /// <summary>
        /// Takes the islands round texts out of the areas found by points picked, as AutoCAD 2021 does when Select objects is
        /// answered after them, with nothing selected too: of a rectangle with a text and a circle in it, picked inside, the
        /// hatch keeps the circle alone. A point picked afterwards finds its texts again.
        /// </summary>
        private static void DropPickedTextIslands(List<IReadOnlyList<CadBoundaryLoop>> picks)
        {
            for (int i = 0; i < picks.Count; i++)
            {
                if (picks[i].Any(l => l.IsTextbox && !l.Selected))
                {
                    picks[i] = picks[i].Where(l => !l.IsTextbox || l.Selected).ToList().AsReadOnly();
                }
            }
        }

        /// <summary>
        /// Whether the outer loop of a new area is one of the outer loops of the areas already picked: the same objects round the
        /// same shape. An object selected round it says nothing, as AutoCAD 2021 takes a point in it after.
        /// </summary>
        private static bool Specified(
            List<IReadOnlyList<CadBoundaryLoop>> picks,
            CadBoundaryLoop outer,
            Tolerance tolerance
        )
        {
            double tol = Math.Max(tolerance.EqualPoint, 1E-9);
            string sources = string.Join(",", outer.Sources.OrderBy(s => s, StringComparer.Ordinal));

            foreach (IReadOnlyList<CadBoundaryLoop> pick in picks)
            {
                foreach (CadBoundaryLoop loop in pick)
                {
                    if (loop.Depth != 0 || loop.Selected)
                    {
                        continue;
                    }

                    if (string.Join(",", loop.Sources.OrderBy(s => s, StringComparer.Ordinal)) != sources)
                    {
                        continue;
                    }

                    if (loop.Vertices.Count > 0 || outer.Vertices.Count > 0)
                    {
                        if (Copies(loop, outer, tol) && Copies(outer, loop, tol))
                        {
                            return true;
                        }
                    }
                    else if (Math.Abs(loop.Area - outer.Area) <= tol * tol + tol * Math.Sqrt(Math.Abs(outer.Area)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// The Advanced options of -HATCH, each asked as AutoCAD asks it, until Enter: Boundary set
        /// (<see cref="HatchBoundarySet"/>), "Retain derived boundaries? [Yes/No] &lt;N&gt;:", "Do you want island detection?
        /// [Yes/No] &lt;Y&gt;:", "Enter hatching style [Ignore/Outer/Normal] &lt;Outer&gt;:" at HPISLANDDETECTION 1, "Do you want associativity?
        /// [Yes/No] &lt;Y&gt;:", Gap tolerance (<see cref="HatchGapTolerance"/>) and "Create separate hatches? [Yes/No]
        /// &lt;N&gt;:".
        /// </summary>
        private static IEnumerable<CadPrompt> HatchAdvanced(
            CadCommandContext c,
            CadHatchSettings settings,
            HatchRun run
        )
        {
            while (true)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[]
                    {
                        "Boundary set",
                        "Retain boundary",
                        "Island detection",
                        "Style",
                        "Associativity",
                        "Gap tolerance",
                        "separate Hatches",
                    }
                );

                if (c.Input.Is("Boundary set"))
                {
                    foreach (CadPrompt prompt in HatchBoundarySet(c, run))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Gap tolerance"))
                {
                    foreach (CadPrompt prompt in HatchGapTolerance(c, settings))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Retain boundary"))
                {
                    foreach (
                        CadPrompt prompt in YesNoKept(
                            c,
                            CadTexts.Get("cmd.hatch-typed.retain-derived-boundaries"),
                            HatchRetainKey,
                            0.0
                        )
                    )
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Island detection"))
                {
                    foreach (
                        CadPrompt prompt in YesNoKept(
                            c,
                            CadTexts.Get("cmd.hatch-typed.do-you-want-island-detection"),
                            HatchIslandsKey,
                            1.0
                        )
                    )
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Style"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.hatch-typed.enter-hatching-style"),
                        new[] { "Ignore", "Outer", "Normal" },
                        settings.IslandStyle.ToString()
                    );

                    if (c.Input.Is("Ignore"))
                    {
                        settings.IslandStyle = DxfHatchStyle.Ignore;
                    }
                    else if (c.Input.Is("Outer"))
                    {
                        settings.IslandStyle = DxfHatchStyle.Outer;
                    }
                    else if (c.Input.Is("Normal"))
                    {
                        settings.IslandStyle = DxfHatchStyle.Normal;
                    }
                }
                else if (c.Input.Is("Associativity"))
                {
                    yield return CadPrompt
                        .ForKeyword(
                            CadTexts.Get("cmd.hatch-typed.do-you-want-associativity"),
                            new[] { "Yes", "No" },
                            settings.Associative ? "Y" : "N"
                        )
                        .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                    if (c.Input.Is("Yes") || c.Input.Is("No"))
                    {
                        settings.Associative = c.Input.Is("Yes");
                    }
                }
                else if (c.Input.Is("separate Hatches"))
                {
                    foreach (
                        CadPrompt prompt in YesNoKept(
                            c,
                            CadTexts.Get("cmd.hatch-typed.create-separate-hatches"),
                            HatchSeparateKey,
                            0.0
                        )
                    )
                    {
                        yield return prompt;
                    }
                }
                else
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// The loops of the closed objects a Select objects answer took, in the order the objects were selected, which a hatch lists
        /// its loops in as AutoCAD 2021 does (console, l2p2 pg and pi: three rectangles picked 3, 1, 2 give loops 3, 1, 2, a
        /// rectangle in a rectangle picked inner first its inner loop first; ALL gives the newest object first), the nesting alone
        /// flagging them. <see cref="CadBoundaryFinder.FromObjects"/> gives them outermost first, which the other commands that
        /// select objects for a boundary keep; the answer's handles are taken in their own order where the order picked is not known.
        /// </summary>
        private static IReadOnlyList<CadBoundaryLoop> LoopsOfSelected(CadCommandContext c, out int passed)
        {
            IReadOnlyList<string> order = AsSelected(c.Input);
            // AutoCAD 2021 minds the heights of the ends for a solid or gradient fill, not for a pattern.
            CadHatchType fill = c.Document.HatchSettings.Type;
            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.LoopsOfObjects(
                c.Document,
                order,
                c.Session.Tolerance,
                false,
                out passed,
                plan: true,
                byHeight: fill == CadHatchType.Solid || fill == CadHatchType.Gradient
            );
            int PlaceOf(CadBoundaryLoop loop)
            {
                for (int i = 0; i < order.Count; i++)
                {
                    if (
                        loop.Sources.Count > 0
                        && loop.Sources.Any(s => string.Equals(order[i], s, StringComparison.OrdinalIgnoreCase))
                    )
                    {
                        return i;
                    }
                }

                return int.MaxValue;
            }

            return loops.OrderBy(PlaceOf).ToList().AsReadOnly();
        }

        // The handles of a Select objects answer in the order selected, by which open objects standing apart in height are
        // joined or not for a solid fill; their own order where the order picked is not known.
        private static IReadOnlyList<string> AsSelected(CadInput input) =>
            input.PickOrder.Count == input.Handles.Count ? input.PickOrder : input.Handles;

        /// <summary>A Yes/No asked and kept in the session's memory under a key; the start is shown as its letter, as AutoCAD writes &lt;Y&gt;.</summary>
        private static IEnumerable<CadPrompt> YesNoKept(CadCommandContext c, string message, string key, double start)
        {
            yield return CadPrompt
                .ForKeyword(message, new[] { "Yes", "No" }, c.Remembered(key, start) != 0.0 ? "Y" : "N")
                .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

            if (c.Input.Is("Yes") || c.Input.Is("No"))
            {
                c.Remember(key, c.Input.Is("Yes") ? 1.0 : 0.0);
            }
        }

        /// <summary>
        /// Splits a pick for HPSEPARATE = 1 into one area per outer loop, with its enclosed islands. An island AutoCAD 2021
        /// flags External too (<see cref="CadBoundaryFinder"/>) is an area of its own as well, and is left out of the loop
        /// round it; what lies inside it is in both.
        /// </summary>
        private static IEnumerable<IReadOnlyList<CadBoundaryLoop>> SplitSeparateAreas(
            IReadOnlyList<CadBoundaryLoop> pick,
            double tolerance
        )
        {
            var roots = new List<CadBoundaryLoop>();

            foreach (CadBoundaryLoop loop in pick)
            {
                if (IsSeparateRoot(loop))
                {
                    roots.Add(loop);
                }
            }

            if (roots.Count <= 1)
            {
                yield return pick;
                yield break;
            }

            foreach (CadBoundaryLoop root in roots)
            {
                var area = new List<CadBoundaryLoop> { root };

                foreach (CadBoundaryLoop loop in pick)
                {
                    if (!IsSeparateRoot(loop) && Nested(loop, root, tolerance))
                    {
                        area.Add(loop);
                    }
                }

                // In a hatch split so AutoCAD 2021 flags every loop but its outer one Outermost (16): of four concentric
                // circles 40, 20, 10 and 5 the two hatches are flagged [1, 16, 16] and [17, 16, 16].
                foreach (CadBoundaryLoop loop in area)
                {
                    if (loop != root && loop.Depth > 1)
                    {
                        loop.Depth = 1;
                    }
                }

                yield return area.AsReadOnly();
            }

            bool IsSeparateRoot(CadBoundaryLoop loop) =>
                loop.Depth == 0 || loop.Flags == (DxfHatchLoopTypes.External | DxfHatchLoopTypes.Outermost);
        }

        /// <summary>
        /// Makes the hatches of the picks as one undo step: one hatch of every pick, or one of each pick where they are to be
        /// separate; the loops of each kept as its island style keeps them; polylines of the loops kept as well where the
        /// derived boundaries are retained; each hatch put in the draw order <paramref name="order"/> names (an index of
        /// <see cref="HatchOrders"/>): behind or in front of the lowest or topmost object of its boundary, or to the back or the front.
        /// </summary>
        private static void MakeHatches(
            CadCommandContext c,
            List<IReadOnlyList<CadBoundaryLoop>> picks,
            CadHatchSettings settings,
            bool separate,
            bool retain,
            int order,
            HatchRun run
        )
        {
            // Open objects alone take no fill of colour, and one open edge alone no pattern, as AutoCAD 2021: the four lines of a
            // block are hatched with ANSI31 and refused with SOLID; beside a closed loop they are kept in either.
            bool fill = settings.Type == CadHatchType.Solid || settings.Type == CadHatchType.Gradient;

            if (
                picks.TrueForAll(pick => pick.All(l => l.IsOpen))
                && (fill || (picks.Count == 1 && picks[0].Count == 1 && picks[0][0].Edges?.Count == 1))
            )
            {
                c.Write(UnableToFill(fill));
                return;
            }

            var groups = new List<List<IReadOnlyList<CadBoundaryLoop>>>();

            if (separate)
            {
                double tol = Math.Max(c.Session.Tolerance.EqualPoint, 1E-9);

                foreach (IReadOnlyList<CadBoundaryLoop> pick in picks)
                {
                    foreach (IReadOnlyList<CadBoundaryLoop> area in SplitSeparateAreas(pick, tol))
                    {
                        groups.Add(new List<IReadOnlyList<CadBoundaryLoop>> { area });
                    }
                }
            }
            else
            {
                groups.Add(picks);
            }

            // AutoCAD 2021 computes HPORIGINMODE 1..5 from the combined extents of all loops in the run,
            // even when Create separate hatches (HPSEPARATE = 1) splits them into separate hatch entities.
            CadHatchSettings resolved = WithOrigin(settings, KeptLoops(picks), run.OriginOnce);
            string fault = null;
            int retainedRegions = 0;
            int regionsAsAsked = 0;

            // As AutoCAD's HPBOUND: the boundaries kept are regions at 0, else polylines of the kind PLINETYPE asks.
            bool asRegion = IsBoundaryRegion(c);
            CadEditResult result = c.Apply(null, s =>
            {
                var placement = new HatchPlacement(c, s, order);

                foreach (List<IReadOnlyList<CadBoundaryLoop>> group in groups)
                {
                    List<CadBoundaryLoop> loops = KeptLoops(group);

                    // The polylines of the shapes drawn and the derived boundaries kept under HPBOUNDRETAIN are made before
                    // the hatch, as AutoCAD makes them, so that an associative hatch follows them. Selected objects are never
                    // duplicated by HPBOUNDRETAIN.
                    Dictionary<CadBoundaryLoop, DxfPolyline> drawnPolylines = AppendDrawnPolylines(
                        c,
                        s,
                        run,
                        group.SelectMany(p => p)
                    );
                    var retained = new Dictionary<CadBoundaryLoop, IReadOnlyList<DxfEntity>>(drawnPolylines.Count);

                    foreach (KeyValuePair<CadBoundaryLoop, DxfPolyline> pair in drawnPolylines)
                    {
                        retained[pair.Key] = new DxfEntity[] { pair.Value };
                    }

                    if (retain)
                    {
                        foreach (CadBoundaryLoop loop in loops)
                        {
                            if (loop.Selected || run.Drawn.Contains(loop))
                            {
                                continue;
                            }

                            if (loop.Vertices.Count > 0 && !asRegion)
                            {
                                DxfCurve kept = OfPlineType(c, Current(c, LoopPolyline(loop, DrawingElevation(c))));
                                s.Append(c.Space, kept);
                                retained[loop] = new DxfEntity[] { kept };
                                continue;
                            }

                            // AutoCAD 2021 derives a REGION when HPBOUND is 0, and also when a polyline cannot represent a
                            // picked ellipse/spline boundary, and associates the hatch with it; fall back to exact analytic
                            // curve entities where no region is made (an R12 drawing, or a loop the library refuses), and to the
                            // polyline of a loop that has one where regions are not.
                            DxfUnknownEntity regionEntity = TryRetainCurveRegion(c, loop);

                            if (regionEntity != null)
                            {
                                s.Append(c.Space, regionEntity);
                                retained[loop] = new DxfEntity[] { regionEntity };

                                if (asRegion)
                                {
                                    regionsAsAsked++;
                                }
                                else
                                {
                                    retainedRegions++;
                                }

                                continue;
                            }

                            if (loop.Vertices.Count > 0)
                            {
                                DxfCurve kept = OfPlineType(c, Current(c, LoopPolyline(loop, DrawingElevation(c))));
                                s.Append(c.Space, kept);
                                retained[loop] = new DxfEntity[] { kept };
                                continue;
                            }

                            List<DxfEntity> curveEntities = CadHatchBoundaries.BoundaryEntitiesOfLoop(
                                loop,
                                c.Session.Tolerance
                            );

                            if (curveEntities != null && curveEntities.Count > 0)
                            {
                                RaiseToPlane(c, curveEntities);
                                var appended = new List<DxfEntity>(curveEntities.Count);

                                foreach (DxfEntity entity in curveEntities)
                                {
                                    appended.Add(s.Append(c.Space, Current(c, entity)));
                                }

                                retained[loop] = appended;
                            }
                        }
                    }

                    DxfHatch hatch = AppendHatch(c, s, loops, resolved, null, run, retained, out string made);
                    fault = fault ?? made;

                    placement.Place(hatch, loops);
                }

                placement.Finish();

                // The shapes drawn that no hatch took are kept as well.
                AppendDrawnPolylines(c, s, run, run.Drawn);
            });

            for (int i = 0; result.Succeeded && i < regionsAsAsked; i++)
            {
                c.Write(CadTexts.Get("cmd.hatch-typed.1-loop-extracted"));
                c.Write(CadTexts.Get("cmd.hatch-typed.1-region-created"));
            }

            if (result.Succeeded && retainedRegions > 0)
            {
                c.Write(CadTexts.Get("cmd.hatch-typed.polyline-boundary-could-not-be-derived"));
            }

            if (fault != null)
            {
                c.Write(fault);
            }

            if (!result.Succeeded && result.Message != null)
            {
                c.Write(result.Message);
            }
        }

        private static DxfUnknownEntity TryRetainCurveRegion(CadCommandContext c, CadBoundaryLoop loop)
        {
            List<DxfCurve> curves = BoundaryRegionCurves(c, loop);

            if (curves == null || curves.Count == 0)
            {
                return null;
            }

            try
            {
                DxfRegionShape shape = TracedShape(curves, null, c.Session.Tolerance);
                return Current(c, DxfUnknownEntity.CreateRegion(shape, c.Database));
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException)
            {
                return null;
            }
        }
    }
}
